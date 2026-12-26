"""用临时记录、模拟时间和短命的 Python 子进程验证时限，绝不调用 Unity。"""
from contextlib import redirect_stdout
from datetime import datetime, timezone
import io
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import unittest
from unittest.mock import patch

import spec_budget as budget


class BudgetTest(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name) / "local-test"
        self.t = 100000

    def call(self, *args):
        with (patch.object(sys, "argv", ["spec_budget.py", self.folder.name, *args]),
              patch.object(budget, "directory", return_value=self.folder),
              patch.object(budget.time, "time", return_value=self.t),
              redirect_stdout(io.StringIO())):
            if args[0] == "start":
                # 历史判例直接构造无版本原表，生产入口不再允许新建这种记录。
                reason = args[args.index("--reason") + 1] if "--reason" in args else ""
                plan = [args[i + 1] for i, arg in enumerate(args) if arg == "--allow"]
                budget.start(self.folder, args[2], budget.plan(plan, reason), reason)
                return budget.status(self.folder)
            return budget.main()

    def start(self, *args):
        return self.call("start", "--since", datetime.fromtimestamp(100000, timezone.utc).isoformat(), *args)

    def original(self, spec, exit_code):
        self.folder = self.folder.with_name(spec)
        self.t = budget.ORIGINAL_START[spec]
        since = datetime.fromtimestamp(self.t, timezone.utc).isoformat()
        tank = spec == budget.TANK
        plan = ["--allow", "build=15", "--allow", "benchmark=6"] if tank else ["--allow", "phase2-visual=15"]
        self.call("start", "--since", since, *plan, "--reason", "模拟原始授权")
        self.call("freeze")
        with patch.object(budget, "run_until", return_value=exit_code):
            self.call("run", *(["build", *budget.TANK_BUILD] if tank else ["phase2-visual"]))
        self.call("close")
        os.utime(self.folder / "closed", (self.t, self.t))
        self.t += 86400
        return [budget.FOLLOWUP, "--since", datetime.fromtimestamp(self.t, timezone.utc).isoformat()]

    def test_film_recheck_history_order_revision_and_credentials(self):
        self.t = int(time.time()) - 120
        since = datetime.fromtimestamp(self.t, timezone.utc).isoformat()
        originals = {}
        for spec in budget.FILM_HISTORY:
            self.folder = self.folder.with_name(spec)
            self.call("start", "--since", since)
            self.call("freeze")
            self.call("close")
            os.utime(self.folder / "closed", (self.t, self.t))
            state = self.folder / "state.json"
            data = budget.load(self.folder)
            data["runs"] = [dict(start=self.t, end=self.t)]
            budget.save(self.folder, data)
            originals[spec] = state.read_bytes()
        fingerprints = {s: budget.hashlib.sha256(b).hexdigest() for s, b in originals.items()}
        claim = [budget.FILM_NOTE, "--since", since]
        head = "a" * 40
        with self.assertRaises(ValueError):
            self.call(*claim)

        def run(cmd, deadline, cancelled, cwd, env):
            kind = self.kind
            self.assertEqual(deadline, self.t + {"allies": 1500, "build": 600, "duel": 2400}[kind])
            self.assertEqual(env["RTS_PHASE2_FOLLOWUP"], budget.FILM_NOTE)
            with patch.dict(os.environ, env):
                self.call("check", kind)
                with patch.dict(os.environ, RTS_PHASE2_FOLLOWUP=""), self.assertRaises(ValueError):
                    self.call("check", kind)
            return 0

        with (patch.dict(budget.FILM_HISTORY, fingerprints),
              patch.object(budget, "git", return_value="changed"),
              patch("film.capture.parent", return_value=head) as parent,
              patch.object(budget, "run_until", side_effect=run) as runner):
            self.folder = self.folder.with_name(budget.FILM)
            with self.assertRaises(ValueError):
                self.call(*claim)
            self.folder = self.folder.with_name(budget.DIGEST_SPEC)
            self.call(*claim)
            self.call("freeze")
            with self.assertRaises(ValueError):
                self.call("run", "allies")
            self.kind = "allies"
            self.call("run", "allies", "--film-digests")
            self.call("close")
            with self.assertRaises(FileExistsError):
                self.call(*claim)
            self.folder = self.folder.with_name(budget.FILM)
            parent.return_value = "b" * 40
            with self.assertRaises(ValueError):
                self.call(*claim)
            parent.return_value = head
            self.call(*claim)
            self.call("freeze")
            root = "Builds/Films/local-phase2-1-9-film-recheck"
            duel = ["run", "duel", "-Film", "-IncludeTeamMatch", "-Player", root + "/Windows/RTS_Demo.exe",
                    "-Commit", head, "-Output", root + "/Capture"]
            for args in (duel, ["run", "build"], ["run", "quick"]):
                with self.assertRaises(ValueError):
                    self.call(*args)
            self.kind = "build"
            self.call("run", "build", "-Film")
            with self.assertRaises(ValueError):
                self.call(*duel[:-1], "Builds/Films/local-phase2-1-9/Capture")
            self.kind = "duel"
            self.call(*duel)
            with self.assertRaises(ValueError):
                self.call(*duel)
            self.call("close")
            with self.assertRaises(FileExistsError):
                self.call(*claim)
            self.assertEqual(runner.call_count, 3)
            for spec, before in originals.items():
                self.assertEqual((self.folder.with_name(spec) / "state.json").read_bytes(), before)

    def test_followup_rejects_unrelated_or_ineligible_history(self):
        self.start()
        self.call("close")
        with self.assertRaises(ValueError):
            self.call(budget.FOLLOWUP, "--since", datetime.fromtimestamp(self.t, timezone.utc).isoformat())
        claim = self.original(budget.TANK, 0)
        with self.assertRaises(ValueError):
            self.call(*claim)
        data = budget.load(self.folder)
        data["runs"][0]["exit"] = 1
        data["runs"].append(dict(data["runs"][0], kind="benchmark"))
        budget.save(self.folder, data)
        with self.assertRaises(ValueError):
            self.call(*claim)
        self.assertFalse((self.folder / budget.FOLLOWUP).exists())

    def test_followup_visual_once_preserves_original_and_credentials(self):
        for spec in budget.VISUAL_SPECS:
            claim = self.original(spec, 0)
            state, closed = self.folder / "state.json", self.folder / "closed"
            before = state.read_bytes(), closed.stat().st_mtime_ns
            self.assertEqual(self.call(*claim), 0)
            with self.assertRaises(FileExistsError):
                self.call(*claim)

            def capture(cmd, deadline, cancelled, cwd, env):
                self.assertEqual(env["RTS_SPEC_ID"], spec)
                self.assertEqual(env["RTS_PHASE2_FOLLOWUP"], budget.FOLLOWUP)
                self.assertEqual(deadline, self.t + 900)
                with patch.dict(os.environ, env):
                    self.assertEqual(self.call("check", "phase2-visual"), 0)
                return 0

            with patch.object(budget, "phase2_ready"), patch.object(budget, "run_until", side_effect=capture) as run:
                with self.assertRaises(ValueError):
                    self.call("run", "quick")
                self.call("freeze")
                self.call("run", "phase2-visual")
                with self.assertRaises(ValueError):
                    self.call("run", "phase2-visual")
                run.assert_called_once()
            self.call("close")
            self.assertEqual(self.call("status"), 1)
            with self.assertRaises(FileExistsError):
                self.call(*claim)
            self.assertEqual(before, (state.read_bytes(), closed.stat().st_mtime_ns))

    def test_followup_tank_requires_successful_build_and_fixed_profile(self):
        self.call(*self.original(budget.TANK, 1))
        self.call("freeze")
        with patch.object(budget, "phase2_ready"), patch.object(budget, "run_until", return_value=0) as run:
            for args in (["build", "-Development"], ["benchmark", *budget.TANK_PROFILE], ["focus"]):
                with self.assertRaises(ValueError):
                    self.call("run", *args)
            self.call("run", "build", *budget.TANK_BUILD)
            self.assertEqual(run.call_args.args[1], self.t + 900)
            for args in (["build", *budget.TANK_BUILD], ["benchmark", *budget.TANK_PROFILE, "--reuse"]):
                with self.assertRaises(ValueError):
                    self.call("run", *args)
            self.call("run", "benchmark", *budget.TANK_PROFILE)
            self.assertEqual(run.call_args.args[1], self.t + 360)
            self.assertEqual(run.call_args.args[0][-len(budget.TANK_ARGS):], budget.TANK_ARGS)
            with self.assertRaises(ValueError):
                self.call("run", "benchmark", *budget.TANK_PROFILE)
            self.assertEqual(run.call_count, 2)

    def test_followup_failed_rebuild_stops_sampling(self):
        self.call(*self.original(budget.TANK, 1))
        self.call("freeze")
        with patch.object(budget, "phase2_ready"), patch.object(budget, "run_until", return_value=1) as run:
            self.call("run", "build", *budget.TANK_BUILD)
            with self.assertRaises(ValueError):
                self.call("run", "benchmark", *budget.TANK_PROFILE)
            run.assert_called_once()

    def recheck_claim(self):
        self.original(budget.TANK, 1)
        self.t = 1798106371.751703
        self.call(budget.FOLLOWUP, "--since", datetime.fromtimestamp(self.t, timezone.utc).isoformat())
        self.call("freeze")
        with patch.object(budget, "phase2_ready"), patch.object(budget, "run_until", side_effect=[0, 1]):
            self.call("run", "build", *budget.TANK_BUILD)
            self.call("run", "benchmark", *budget.TANK_PROFILE)
        self.call("close")
        self.t = int(self.t) + 10
        os.utime(self.folder / budget.FOLLOWUP / "closed", (self.t, self.t))
        self.t += 60
        return ["recheck-20261224", "--since", datetime.fromtimestamp(self.t, timezone.utc).isoformat()]

    def test_recheck_requires_exact_closed_tank_history(self):
        claim = self.recheck_claim()
        previous = self.folder / budget.FOLLOWUP
        with self.assertRaises(ValueError):
            self.call(*claim[:2], datetime.fromtimestamp(self.t - 61, timezone.utc).isoformat())
        state = previous / "state.json"
        before = state.read_bytes()
        for index, changes in [(None, dict(start=1798106371.751702)), (None, dict(frozen=None)),
                               (None, dict(limits={"build": 900, "benchmark": 361})),
                               (0, dict(exit=1)), (0, dict(args=budget.TANK_BUILD[::-1])),
                               (1, dict(kind="build")), (1, dict(args=budget.TANK_PROFILE)),
                               (1, dict(exit=0)), (1, dict(interrupted=True))]:
            with self.subTest(index=index, changes=changes):
                with patch.object(budget.time, "time", return_value=self.t):
                    data = budget.load(previous)
                (data if index is None else data["runs"][index]).update(changes)
                budget.save(previous, data)
                with self.assertRaises(ValueError):
                    self.call(*claim)
                state.write_bytes(before)
        (previous / "closed").unlink()
        with self.assertRaises(ValueError):
            self.call(*claim)
        self.assertFalse((self.folder / budget.RECHECK).exists())
        self.original("local-phase2-v-1", 0)
        with self.assertRaises(ValueError):
            self.call(*claim)

    def test_recheck_isolated_paths_credentials_and_single_use(self):
        claim = self.recheck_claim()
        files = [folder / name for folder in (self.folder, self.folder / budget.FOLLOWUP)
                 for name in ("state.json", "closed")]
        before = [(p.read_bytes(), p.stat().st_mtime_ns) for p in files]
        self.assertEqual(self.call(*claim), 0)
        with patch.object(budget.time, "time", return_value=self.t):
            self.assertEqual(budget.active_folder(self.folder), self.folder / "recheck-20261224")
        with self.assertRaises(FileExistsError):
            self.call(*claim)

        def capture(cmd, deadline, cancelled, cwd, env):
            self.assertEqual(env["RTS_SPEC_ID"], budget.TANK)
            self.assertEqual(env["RTS_PHASE2_FOLLOWUP"], "recheck-20261224")
            build = cmd[0] == "pwsh"
            kind = "build" if build else "benchmark"
            self.assertEqual(deadline, self.t + (900 if build else 360))
            if build:
                self.assertEqual(cmd[-2:], ["-Development", "-TankDiagnostic"])
            else:
                self.assertEqual(cmd[-8:], ["--profile", "phase2-tank", "--player",
                    "Builds/Diagnostics/tank-local-phase2-1-7b-recheck-20261224/Windows/RTS_Demo.exe",
                    "--out", "Builds/Benchmarks/local-phase2-1-7b-recheck-20261224", "--budget-minutes", "5"])
            with patch.dict(os.environ, env):
                self.assertEqual(self.call("check", kind), 0)
                with patch.dict(os.environ, RTS_PHASE2_FOLLOWUP=budget.FOLLOWUP), self.assertRaises(ValueError):
                    self.call("check", kind)
            return 0

        build = ["run", "build", *budget.TANK_BUILD]
        sample = ["run", "benchmark", *budget.TANK_PROFILE]
        with patch.object(budget, "phase2_ready") as ready, patch.object(budget, "run_until", side_effect=capture) as run:
            with self.assertRaises(ValueError):
                self.call(*build)
            self.call("freeze")
            for args in (sample, ["run", "quick"], ["run", "build", "-Development"]):
                with self.assertRaises(ValueError):
                    self.call(*args)
            self.call(*build)
            for args in (build, ["run", "benchmark", *budget.TANK_ARGS], [*sample, "--reuse"]):
                with self.assertRaises(ValueError):
                    self.call(*args)
            self.call(*sample)
            ready.assert_called_with(budget.TANK)
            with self.assertRaises(ValueError):
                self.call(*sample)
            self.assertEqual(run.call_count, 2)
        self.call("close")
        self.assertEqual(self.call("status"), 1)
        with self.assertRaises(FileExistsError):
            self.call(*claim)
        self.assertEqual(before, [(p.read_bytes(), p.stat().st_mtime_ns) for p in files])

    def test_recheck_failed_build_blocks_sampling(self):
        self.call(*self.recheck_claim())
        self.call("freeze")
        with patch.object(budget, "phase2_ready"), patch.object(budget, "run_until", return_value=1) as run:
            self.call("run", "build", *budget.TANK_BUILD)
            with self.assertRaises(ValueError):
                self.call("run", "benchmark", *budget.TANK_PROFILE)
            run.assert_called_once()

    def retest_claim(self, code=1):
        self.recheck_claim()
        self.t = budget.TANK_RECHECK_START
        self.call(budget.RECHECK, "--since", datetime.fromtimestamp(self.t, timezone.utc).isoformat())
        self.call("freeze")
        with patch.object(budget, "phase2_ready"), patch.object(budget, "run_until", side_effect=[0, code]):
            self.call("run", "build", *budget.TANK_BUILD)
            self.call("run", "benchmark", *budget.TANK_PROFILE)
        self.call("close")
        os.utime(self.folder / budget.RECHECK / "closed", (self.t, self.t))
        self.t += 60
        return ["retest", "--since", datetime.fromtimestamp(self.t, timezone.utc).isoformat(),
                "--reason", "修正千辆中景采样窗口", "--fix", "a" * 7]

    def test_retest_requires_closed_failure(self):
        claim = self.retest_claim(code=0)
        previous = self.folder / budget.RECHECK
        with patch.object(budget, "tank_fix") as fix:
            with self.assertRaises(ValueError):
                self.call(*claim)
            (previous / "closed").unlink()
            with self.assertRaises(ValueError):
                self.call(*claim)
            fix.assert_not_called()

    def test_retest_rejects_old_unrelated_or_unmerged_change(self):
        claim = self.retest_claim()
        branch = "QzKING2023/phase2"
        commit = f"{'a' * 40} {int(self.t) - 1} {'b' * 40}"
        change = "+++ b/Assets/RtsDemo/Presentation/Spectator/Benchmark4v4Controller.cs\n+if (args.TankCheck)"
        for replies, error in [
                (["other"], ValueError),
                ([branch, f"{'a' * 40} 1000 {'b' * 40}"], ValueError),
                ([branch, commit, "", subprocess.CalledProcessError(1, "git")], subprocess.CalledProcessError),
                ([branch, commit, "", "", change.replace("TankCheck", "EqualWork"), change], ValueError),
                ([branch, commit, "", "", change, ""], ValueError)]:
            with patch.object(budget, "git", side_effect=replies), self.assertRaises(error):
                self.call(*claim)
        self.assertFalse(list(self.folder.glob("retest-*")))
        with patch.object(budget, "git", side_effect=[branch, commit, "", "", change, change]):
            self.assertEqual(self.call(*claim), 0)

    def test_retest_chain_fixed_commands_and_recovery(self):
        claim = self.retest_claim()
        old = self.folder / budget.RECHECK / "state.json"
        before = old.read_bytes()
        note = "retest-" + "a" * 40
        build = ["run", "build", *budget.TANK_BUILD]
        sample = ["run", "benchmark", *budget.TANK_PROFILE]

        def capture(cmd, deadline, cancelled, cwd, env):
            self.assertEqual(env["RTS_PHASE2_FOLLOWUP"], note)
            kind = "build" if cmd[0] == "pwsh" else "benchmark"
            with patch.dict(os.environ, env):
                self.assertEqual(self.call("check", kind), 0)
                with patch.dict(os.environ, RTS_PHASE2_FOLLOWUP=budget.RECHECK), self.assertRaises(ValueError):
                    self.call("check", kind)
            self.assertEqual(deadline, self.t + (900 if kind == "build" else 360))
            if kind == "benchmark":
                self.assertEqual(cmd[-8:], budget.tank_args(note))
                return 1
            return 0

        with (patch.object(budget, "phase2_ready"), patch.object(budget, "git", return_value="b" * 40),
              patch.object(budget, "tank_fix", return_value="a" * 40) as fix,
              patch.object(budget, "run_until", side_effect=capture) as run):
            self.call(*claim)
            for args in (claim, build):
                with self.assertRaises(ValueError):
                    self.call(*args)
            self.call("freeze")
            with self.assertRaises(ValueError):
                self.call(*sample)
            self.call(*build)
            with self.assertRaises(ValueError):
                self.call(*build)
            self.assertEqual(self.call(*sample), 1)
            with self.assertRaises(ValueError):
                self.call(*sample)
            self.assertEqual(run.call_count, 2)
            self.call("close")
            os.utime(self.folder / note / "closed", (self.t, self.t))
            with self.assertRaises(FileExistsError):
                self.call(*claim)
            fix.return_value = "c" * 40
            self.call(*claim[:-1], "c" * 7)
            self.assertEqual(fix.call_args.args[1], "b" * 40)
        with patch.object(budget.time, "time", return_value=self.t), patch.object(budget, "git") as git:
            self.assertEqual(budget.active_folder(self.folder), self.folder / ("retest-" + "c" * 40))
            git.assert_not_called()
        self.assertEqual(old.read_bytes(), before)

    def test_visual_check_is_bound_to_one_frozen_v1_run(self):
        self.folder = self.folder.with_name("local-phase2-v-1")
        self.assertEqual(budget.VISUAL_SPECS[self.folder.name],
                         ("V-1", ("visual", "1-8a", "1-8b", "1-8c", "1-8d", "visual-samples")))
        self.check_visual_limits(["--allow", "phase2-visual=15", "--reason", "测试临时记录"])

    def test_visual_check_is_bound_to_one_frozen_v2_run(self):
        options = ["--allow", "phase2-visual=15", "--reason", "测试临时记录"]
        with self.assertRaises(ValueError):
            self.start(*options)
        self.folder = self.folder.with_name("local-phase2-v-2")
        self.check_visual_limits(options)

    def test_visual_check_is_bound_to_one_frozen_v3_run(self):
        self.folder = self.folder.with_name("local-phase2-v-3")
        self.check_visual_limits(["--allow", "phase2-visual=15", "--reason", "测试临时记录"])

    def test_canal_capture_requires_frozen_revision_and_one_fixed_run(self):
        self.folder = self.folder.with_name("local-phase2-v-4")
        self.check_fixed_capture()

    def test_water_capture_requires_frozen_revision_and_one_fixed_run(self):
        self.folder = self.folder.with_name("local-phase2-v-5")
        self.assertEqual(budget.VISUAL_SPECS[self.folder.name],
                         ("V-5", ("visual", "3-2a", "3-2b", "visual-water")))
        self.check_fixed_capture()

    def test_combat_capture_requires_frozen_revision_and_one_fixed_run(self):
        self.folder = self.folder.with_name("local-phase2-v-6")
        self.assertEqual(budget.VISUAL_SPECS[self.folder.name],
                         ("V-6", ("visual", "3-3b", "3-4", "3-5a", "3-5b", "3-6a", "3-6b", "visual-combat")))
        self.check_fixed_capture()

    def test_production_capture_requires_frozen_revision_and_one_fixed_run(self):
        self.folder = self.folder.with_name("local-phase2-v-7")
        self.assertEqual(budget.VISUAL_SPECS[self.folder.name],
                         ("V-7", ("visual", "3-7", "3-8a", "3-8b", "visual-production")))
        self.check_fixed_capture()

    def check_fixed_capture(self):
        with (patch.object(budget, "phase2_ready"), patch.object(budget, "git", return_value="a" * 40) as git,
              patch.object(budget, "run_until", return_value=0) as run):
            self.start("--allow", "phase2-visual=15", "--reason", "测试临时记录")
            self.call("freeze")
            git.return_value = "b" * 40
            with self.assertRaises(ValueError):
                self.call("run", "phase2-visual")
            git.return_value = "a" * 40
            with self.assertRaises(ValueError):
                self.call("run", "phase2-visual", "other")
            self.call("run", "phase2-visual")
            with self.assertRaises(ValueError):
                self.call("run", "phase2-visual")
            run.assert_called_once()

    def check_visual_limits(self, options):
        with self.assertRaises(ValueError):
            self.start(*options, "--allow", "build=1")
        with self.assertRaises(ValueError):
            self.start("--allow", "phase2-visual=16", "--reason", "超时")
        self.start(*options)
        with patch.object(budget, "run_until", return_value=0) as run:
            with self.assertRaises(ValueError):
                self.call("run", "phase2-visual")
            self.call("freeze")
            with self.assertRaises(ValueError):
                self.call("run", "phase2-visual", "other")
            self.call("run", "phase2-visual")
            with self.assertRaises(ValueError):
                self.call("run", "phase2-visual")
            run.assert_called_once()

    def test_one_clock_across_invocations_and_no_fresh_start_after_close(self):
        self.start()
        with self.assertRaises(FileExistsError):
            self.start()
        with budget.exclusive(self.folder), self.assertRaises(FileExistsError):
            self.call("run", "quick")
        self.call("close")
        with self.assertRaises(ValueError):
            self.call("run", "quick")
        with self.assertRaises(FileExistsError):
            self.start()
        self.assertEqual(self.call("status"), 1)

    def test_too_late_to_launch_or_freeze(self):
        self.start()
        self.t += 180 * 60 - 299
        with patch.object(budget, "run_until") as run, self.assertRaises(ValueError):
            self.call("run", "quick")
        run.assert_not_called()
        self.t += 299
        self.assertEqual(self.call("status"), 1)
        with self.assertRaises(ValueError):
            self.call("freeze")

    def test_special_is_opt_in_named_once_and_only_after_freeze(self):
        for plan in (["build=10", "duel=41"], ["allies=10", "key=5"], ["build=0"], ["quick=2"]):
            with self.subTest(plan=plan), self.assertRaises(ValueError):
                budget.plan(plan, "理由")
        with self.assertRaises(ValueError):
            self.start("--allow", "duel=10")
        self.start("--allow", "duel=10", "--reason", "模拟明确要求")
        with self.assertRaises(ValueError):
            self.call("run", "duel")
        self.t += 180 * 60 - 1
        self.call("freeze")
        with self.assertRaises(ValueError):
            self.call("freeze")
        with patch.object(budget, "run_until", return_value=0) as run:
            for kind in ("allies", "full", "build", "benchmark", "art"):
                with self.subTest(kind=kind), self.assertRaises(ValueError):
                    self.call("run", kind)
            self.assertEqual(self.call("run", "duel"), 0)
            self.assertEqual(run.call_args.args[1], self.t + 600)
            with self.assertRaises(ValueError):
                self.call("run", "duel")
            run.assert_called_once()
        self.t += 50 * 60
        self.assertEqual(self.call("status"), 1)
        with self.assertRaises(ValueError):
            self.call("run", "quick")
        self.t += 601
        self.assertEqual(self.call("status"), 1)

    def test_two_short_attempts_share_a_limit_and_count_before_freeze(self):
        self.start()
        with patch.object(budget, "run_until", side_effect=[1, 0]) as run:
            self.assertEqual(self.call("run", "quick"), 1)
            self.assertEqual(run.call_args.args[1], self.t + 300)
            self.t += 15
            self.assertEqual(self.call("run", "focus"), 0)
            with self.assertRaises(ValueError):
                self.call("run", "quick")
            self.call("freeze")
            with self.assertRaises(ValueError):
                self.call("run", "full")
            self.assertEqual(run.call_count, 2)
        self.assertEqual(budget.deadlines(budget.load(self.folder))[-1], self.t + 1200)

    def test_early_validation_cannot_be_spent_again(self):
        self.start("--allow", "full=48", "--reason", "测试预留时间")
        def short_check(*args, **kwargs):
            self.t += 160
            budget.time.time.return_value = self.t
            return 0
        with patch.object(budget, "run_until", side_effect=short_check) as check:
            self.call("run", "quick")
            with self.assertRaises(ValueError):
                self.call("run", "quick")
            check.assert_called_once()
        self.t += 140
        self.call("freeze")
        with self.assertRaises(ValueError):
            self.call("run", "full")
        self.assertEqual(budget.deadlines(budget.load(self.folder))[-1], self.t + 3600 - 160)

    def test_cancellation_and_stale_permission_block_restart(self):
        self.start()

        def interrupt(cmd, deadline, cancelled, cwd, env):
            with patch.dict(os.environ, env):
                self.assertEqual(budget.require("quick"), deadline)
                with self.assertRaises(ValueError):
                    budget.require("full")
                self.call("close")
                self.assertTrue(cancelled())
                with self.assertRaises(ValueError):
                    budget.require("quick")
                raise TimeoutError()

        with patch.object(budget, "run_until", side_effect=interrupt), self.assertRaises(TimeoutError):
            self.call("run", "quick")
        self.assertTrue(budget.load(self.folder)["runs"][0]["interrupted"])
        self.assertFalse((self.folder / "busy").exists())

    def test_timeout_blocks_any_next_run(self):
        self.start()
        with patch.object(budget, "run_until", side_effect=TimeoutError) as run:
            with self.assertRaises(TimeoutError):
                self.call("run", "quick")
            self.assertEqual(self.call("status"), 1)
            with self.assertRaises(ValueError):
                self.call("run", "quick")
            run.assert_called_once()

    def test_cancellation_stops_descendants(self):
        # 孙进程如果没有被停止，就会在稍后写下文件。
        ready, late = self.folder.with_suffix(".ready"), self.folder.with_suffix(".late")
        child = ("import time; from pathlib import Path; "
                 f"Path({str(ready)!r}).touch(); time.sleep(.8); Path({str(late)!r}).touch()")
        parent = ("import subprocess, sys; "
                  f"subprocess.call([sys.executable, '-B', '-c', {child!r}])")
        with self.assertRaises(TimeoutError):
            budget.run_until([sys.executable, "-B", "-c", parent], time.time() + 3, ready.exists)
        self.assertTrue(ready.exists())
        time.sleep(.85)
        self.assertFalse(late.exists())
